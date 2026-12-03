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
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-quote-complete" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@techbench.nq", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("quote complete stages 3–6", () => {
  it("document settings, bundles, email templates", async () => {
    const doc = await api("GET", "/api/quote-document");
    expect(doc.status).toBe(200);
    expect(doc.json.validityDays).toBe(14);

    const saved = await api("PUT", "/api/quote-document", { validityDays: 21, showPartQuality: true });
    expect(saved.status).toBe(200);
    expect(saved.json.validityDays).toBe(21);

    const bundles = await api("GET", "/api/repair-bundles");
    expect(bundles.status).toBe(200);
    expect(bundles.json.bundles.length).toBeGreaterThan(0);

    const email = await api("GET", "/api/email-templates");
    expect(email.status).toBe(200);
    expect(email.json.quote).toMatch(/{{quote}}/);
  });

  it("seeds quote options, selects one, and renders richer PDF", async () => {
    const soft = await api("POST", "/api/quotes/soft", {
      customer: { name: "Option Customer", phone: "0400111000" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 15 Pro",
      fault: "Cracked screen",
    });
    expect(soft.status).toBe(200);
    const jobId = soft.json.id;

    const catalogue = await api("GET", "/api/repair-catalogue");
    const screen = catalogue.json.services.find((s: { name: string }) => s.name === "Screen replacement");
    const seeded = await api("POST", `/api/jobs/${jobId}/quote/options/seed`, {
      serviceId: screen.id,
      brand: "Apple",
      model: "iPhone 15 Pro",
    });
    expect(seeded.status).toBe(200);
    expect(seeded.json.options.length).toBeGreaterThanOrEqual(2);

    const pick = seeded.json.options.find((o: { recommended: boolean }) => o.recommended) ?? seeded.json.options[0];
    const selected = await api("POST", `/api/quote-options/${pick.id}/select`, {});
    expect(selected.status).toBe(200);
    expect(selected.json.totalCents).toBeGreaterThan(0);

    const pdf = await app.inject({
      method: "GET",
      url: `/api/jobs/${jobId}/quote.pdf`,
      headers: { authorization: `Bearer ${token}` },
    });
    expect(pdf.statusCode).toBe(200);
    expect(pdf.headers["content-type"]).toMatch(/pdf/);
    expect(pdf.rawBody?.length ?? pdf.body.length).toBeGreaterThan(500);
  });

  it("public enquiry, analytics, print history", async () => {
    const catalogue = await api("GET", "/api/repair-catalogue");
    const screen = catalogue.json.services.find((s: { name: string }) => s.name === "Screen replacement");
    const enquiry = await app.inject({
      method: "POST",
      url: "/api/public/quote-enquiries",
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({
        name: "Website Lead",
        phone: "0400222333",
        brand: "Apple",
        model: "iPhone 15 Pro",
        serviceId: screen.id,
        notes: "Walk-in estimate from site",
      }),
    });
    expect(enquiry.statusCode).toBe(200);
    const enquiryBody = JSON.parse(enquiry.body);
    expect(enquiryBody.message).toMatch(/not a formal/i);

    const list = await api("GET", "/api/quote-enquiries");
    expect(list.status).toBe(200);
    expect(list.json.enquiries.length).toBeGreaterThan(0);

    const report = await api("GET", "/api/reports/quotes");
    expect(report.status).toBe(200);
    expect(report.json).toHaveProperty("conversionRate");

    const csv = await app.inject({
      method: "GET",
      url: "/api/reports/quotes.csv",
      headers: { authorization: `Bearer ${token}` },
    });
    expect(csv.statusCode).toBe(200);
    expect(csv.body).toMatch(/total_issued/);

    const history = await api("GET", "/api/print-queue/history");
    expect(history.status).toBe(200);
    expect(Array.isArray(history.json.items)).toBe(true);
  });
});
