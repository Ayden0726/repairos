import { createHmac } from "node:crypto";
import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { createApp } from "../src/create-app.js";
import { seedSamplePartsForTests } from "../src/commands.js";
import { openMemory } from "../src/db.js";
import type { FastifyInstance } from "fastify";

const PNG = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
const PHONE = "0412000111";

let app: FastifyInstance;
let owner: string;
let tech: string;

async function api(method: string, url: string, token: string | null, body?: unknown, headers: Record<string, string> = {}) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(token ? { authorization: `Bearer ${token}` } : {}),
      ...headers,
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = response.body;
  let json: any = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = null;
  }
  return { status: response.statusCode, json, raw: response.rawPayload };
}

beforeAll(async () => {
  process.env.ALLOW_INSECURE_CUSTOMER_LINKS = "1";
  process.env.SQUARE_WEBHOOK_SECRET = "test-webhook-secret";
  // Pre-3.1.1 suites still exercise terms_delivered_at; modern consent gates are covered in consent-temp-auth.
  process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = "1";
  delete process.env.SQUARE_ACCESS_TOKEN;
  delete process.env.SMS_API_URL;
  const db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `workshop-${Date.now()}`) });
  const setup = await api("POST", "/api/setup", null, { name: "Alex Owner", email: "owner@techbench.test", password: "correct-horse" });
  expect(setup.status).toBe(200);
  expect(setup.json.token).toBeTruthy();
  expect(setup.json.user?.email).toBe("owner@techbench.test");
  const again = await api("POST", "/api/setup", null, { name: "Other", email: "other@techbench.test", password: "correct-horse" });
  expect(again.status).toBe(409);
  const login = await api("POST", "/api/auth/login", null, { email: "owner@techbench.test", password: "correct-horse" });
  owner = login.json.token;
  const bad = await api("POST", "/api/auth/login", null, { email: "owner@techbench.test", password: "wrong-password" });
  expect(bad.status).toBe(401);
  const created = await api("POST", "/api/users", owner, { name: "Taylor Tech", email: "tech@techbench.test", password: "bench-password", role: "technician" });
  expect(created.status).toBe(200);
  const techLogin = await api("POST", "/api/auth/login", null, { email: "tech@techbench.test", password: "bench-password" });
  tech = techLogin.json.token;
  const pinSet = await api("POST", "/api/auth/me/pin", tech, { pin: "4826" });
  expect(pinSet.status).toBe(200);
  expect(pinSet.json.hasPin).toBe(true);
  const staff = await api("GET", "/api/auth/staff", null);
  expect(staff.status).toBe(200);
  const techRow = staff.json.staff.find((s: { email?: string; name: string }) => s.name === "Taylor Tech");
  expect(techRow?.hasPin).toBe(true);
  const pinLogin = await api("POST", "/api/auth/pin-login", null, { userId: techRow.id, pin: "4826" });
  expect(pinLogin.status).toBe(200);
  expect(pinLogin.json.token).toBeTruthy();
  const badPin = await api("POST", "/api/auth/pin-login", null, { userId: techRow.id, pin: "0000" });
  expect(badPin.status).toBe(401);
  // Local reset is allowed in tests (no DATABASE_URL). Confirms we never require a shipped account.
  const discovery = await api("GET", "/api/discovery", null);
  expect(discovery.status).toBe(200);
  expect(discovery.json.pairingCode).toMatch(/^WOS-[A-Z2-9]{4}$/);
  const reset = await api("POST", "/api/setup/erase", null, { confirm: "ERASE" });
  expect(reset.status).toBe(200);
  expect(reset.json.setupNeeded).toBe(true);
  expect(reset.json.pairingCode).toMatch(/^WOS-[A-Z2-9]{4}$/);
  const setupAgain = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner@techbench.test",
    password: "correct-horse",
  });
  expect(setupAgain.status).toBe(200);
  expect(setupAgain.json.token).toBeTruthy();
  owner = setupAgain.json.token;
  // Sample parts are not seeded for real shops — load them only for this acceptance suite (after final setup).
  await seedSamplePartsForTests(db);
  const emptyCheck = await api("GET", "/api/parts", owner);
  expect(emptyCheck.status).toBe(200);
  expect(emptyCheck.json.parts.some((p: { id: string }) => p.id === "part-ip13-oled")).toBe(true);
  const health = await api("GET", "/health", null);
  expect(health.status).toBe(200);
  expect(health.json.version).toBeTruthy();
  expect(health.json.codename).toBeTruthy();
  expect(health.json.pairingCode).toMatch(/^WOS-[A-Z2-9]{4}$/);
  expect(health.json.features?.erase).toBe(true);
  expect(health.json.features?.pairing).toBe(true);
  const ticket = await api("POST", "/api/jobs", owner, {
    customer: { name: "Casey Customer", phone: "0400000000" },
    deviceType: "phone",
    brand: "Apple",
    model: "iPhone 13",
    fault: "Soft OLED",
    intakeMode: "assessment",
    priority: "urgent",
  });
  expect(ticket.status).toBe(200);
  expect(ticket.json.priority).toBe("urgent");
  const wf = await api("GET", `/api/jobs/${ticket.json.id}/workflow`, owner);
  expect(wf.status).toBe(200);
  expect(wf.json.status).toBe("checked_in");
  expect(wf.json.stage).toBe("intake");
  expect(wf.json.priority).toBe("urgent");
  expect(wf.json.allowedStatuses.some((s: { status: string }) => s.status === "diagnosing")).toBe(true);
  const list = await api("GET", "/api/jobs?filter=urgent", owner);
  expect(list.status).toBe(200);
  expect(list.json.jobs.some((j: { id: string }) => j.id === ticket.json.id)).toBe(true);
  const techAgain = await api("POST", "/api/users", owner, {
    name: "Taylor Tech",
    email: "tech@techbench.test",
    password: "bench-password",
    role: "technician",
  });
  expect(techAgain.status).toBe(200);
  const techLoginAgain = await api("POST", "/api/auth/login", null, { email: "tech@techbench.test", password: "bench-password" });
  tech = techLoginAgain.json.token;
});

afterAll(async () => {
  delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
  await app.close();
});

describe("iPhone 13 soft OLED acceptance", () => {
  it("books, quotes, reserves, pays A$108, and hands over", async () => {
    expect((await api("POST", "/api/terms/publish", owner, { legalReviewConfirmed: false })).status).toBe(409);
    expect((await api("POST", "/api/terms/publish", tech, { legalReviewConfirmed: true })).status).toBe(403);
    expect((await api("GET", "/api/reports/profit", tech)).status).toBe(403);
    const published = await api("POST", "/api/terms/publish", owner, { legalReviewConfirmed: true });
    expect(published.status).toBe(200);
    const booked = await api("POST", "/api/appointments", owner, {
      customerName: "Casey Customer",
      customerPhone: PHONE,
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Cracked display",
      startsAt: "2026-11-26T09:00:00+10:00",
      durationMinutes: 45,
    });
    const scheduleBefore = await api("GET", "/api/schedule?date=2026-11-26", owner);
    expect(scheduleBefore.json.workloadMinutes).toBe(45);
    const job = await api("POST", `/api/appointments/${booked.json.id}/convert`, owner, { intakeMode: "repair" });
    expect(job.json.number).toMatch(/^TB-2026-\d{6}$/);
    const scheduleAfter = await api("GET", "/api/schedule?date=2026-11-26", owner);
    expect(scheduleAfter.json.appointments).toHaveLength(0);
    expect(scheduleAfter.json.workloadMinutes).toBe(0);
    const other = await api("POST", "/api/jobs", owner, {
      customer: { name: "Other Person", phone: "0499000000" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Secret other fault",
      intakeMode: "assessment",
    });
    expect((await api("POST", `/api/jobs/${job.json.id}/terms`, owner, { method: "print" })).status).toBe(200);
    const link = await api("POST", `/api/jobs/${job.json.id}/signing-links`, owner, { document: "intake" });
    const page = await app.inject({ method: "GET", url: `/c/${link.json.url.split("/c/")[1]}` });
    expect(page.body).toContain("Cracked display");
    expect(page.body).not.toContain("Secret other fault");
    expect(page.body).toContain("Goods presented for repair may be replaced by refurbished goods");
    expect(page.body).not.toContain(PHONE);
    const signed = await api("POST", `/c/${link.json.url.split("/c/")[1]}`, null, { signerName: "Casey Customer", imageBase64: PNG });
    expect(signed.status).toBe(200);
    expect(signed.raw.toString()).toContain("hand this screen back");
    const replay = await api("POST", `/c/${link.json.url.split("/c/")[1]}`, null, { signerName: "Casey Customer", imageBase64: PNG });
    expect(replay.status).toBe(409);
    await api("POST", `/api/jobs/${job.json.id}/tray`, owner, { location: "B-04" });
    const label = await api("GET", `/api/jobs/${job.json.id}/label.pdf`, owner);
    expect(label.status).toBe(200);
    expect(label.raw.subarray(0, 4).toString()).toBe("%PDF");
    const labelText = pdfText(label.raw);
    expect(labelText).toContain(job.json.number);
    expect(labelText).toContain("B-04");
    expect(labelText).not.toContain(PHONE);
    expect(labelText).not.toContain("Casey");
    const screen = await api("POST", `/api/jobs/${job.json.id}/quote/scan`, owner, { barcode: "9310000000013" });
    expect(screen.status).toBe(200);
    await api("POST", `/api/jobs/${job.json.id}/quote/scan`, owner, { barcode: "9310000000020", presetId: "preset-ip13-soft-oled" });
    const scanned = await api("POST", `/api/jobs/${job.json.id}/quote/scan`, owner, { barcode: "9310000000037", presetId: "preset-ip13-soft-oled" });
    const kinds = scanned.json.lines.map((line: { kind: string }) => line.kind);
    expect(kinds.filter((kind: string) => kind === "labour")).toHaveLength(1);
    expect(kinds.at(-1)).toBe("labour");
    const issued = await api("POST", `/api/jobs/${job.json.id}/quote/issue`, owner);
    expect(issued.json.partsCents).toBe(8800);
    expect(issued.json.labourCents).toBe(5000);
    expect(issued.json.totalCents).toBe(13800);
    const diag = await api("POST", `/api/jobs/${job.json.id}/payments/diagnostic`, owner, { amountCents: 3000, method: "cash" }, { "idempotency-key": "diag-1" });
    expect(diag.status).toBe(200);
    const diagAgain = await api("POST", `/api/jobs/${job.json.id}/payments/diagnostic`, owner, { amountCents: 3000, method: "cash" }, { "idempotency-key": "diag-1" });
    expect(diagAgain.json.paymentId).toBe(diag.json.paymentId);
    const approved = await api("POST", `/api/jobs/${job.json.id}/quote/approve`, owner, {}, { "idempotency-key": "approve-1" });
    expect(approved.status).toBe(200);
    const detail = await api("GET", `/api/jobs/${job.json.id}`, owner);
    expect(detail.json.money.squareRepairCents).toBe(10800);
    expect(detail.json.money.revenueCents).toBe(13800);
    expect(detail.json.job.tray).toBe("B-04");
    const checkout = await api("POST", `/api/invoices/${approved.json.invoiceId}/terminal`, owner, {}, { "idempotency-key": "chk-1" });
    expect(checkout.json.amountCents).toBe(10800);
    expect(checkout.json.currency).toBe("AUD");
    expect(checkout.json.mode).toBe("sandbox");
    expect(checkout.json.status).toBe("pending");
    const confirmed = await api("POST", "/api/square/sandbox/confirm", owner, { checkoutId: checkout.json.checkoutId });
    expect(confirmed.json.status).toBe("confirmed");
    const confirmedAgain = await api("POST", "/api/square/sandbox/confirm", owner, { checkoutId: checkout.json.checkoutId });
    expect(confirmedAgain.json.replay).toBe(true);
    const raw = JSON.stringify({ checkoutId: checkout.json.checkoutId, paymentId: confirmed.json.paymentId ? `pay_${checkout.json.checkoutId}` : `pay_${checkout.json.checkoutId}`, amountCents: 10800, currency: "AUD", status: "COMPLETED" });
    const signature = createHmac("sha256", "test-webhook-secret").update(raw).digest("hex");
    const hook = await app.inject({ method: "POST", url: "/api/webhooks/square", headers: { "content-type": "application/json", "x-workshop-signature": signature }, payload: raw });
    expect(hook.statusCode).toBe(200);
    expect(JSON.parse(hook.body).replay).toBe(true);
    const badHook = await app.inject({
      method: "POST",
      url: "/api/webhooks/square",
      headers: { "content-type": "application/json", "x-workshop-signature": "nope" },
      payload: raw,
    });
    expect(badHook.statusCode).toBe(401);
    const paid = await api("GET", `/api/jobs/${job.json.id}`, owner);
    expect(paid.json.money.squareRepairCents).toBe(0);

    for (const partId of ["part-ip13-oled", "part-seal", "part-adhesive"]) {
      expect((await api("POST", `/api/jobs/${job.json.id}/fit`, owner, { partId, qty: 1 })).status).toBe(200);
    }
    for (const item of paid.json.checks.filter((item: { phase: string }) => item.phase === "post")) {
      expect((await api("POST", `/api/jobs/${job.json.id}/checks`, owner, { itemId: item.id, result: "pass" })).status).toBe(200);
    }
    expect((await api("POST", `/api/jobs/${job.json.id}/status`, owner, { status: "testing" })).status).toBe(200);
    expect((await api("POST", `/api/jobs/${job.json.id}/ready`, owner, {})).status).toBe(200);
    const sms = await api("POST", `/api/jobs/${job.json.id}/messages`, owner, { template: "ready" });
    expect(sms.json.status).toBe("simulated");
    const smsAgain = await api("POST", `/api/jobs/${job.json.id}/messages`, owner, { template: "ready" });
    expect(smsAgain.json.duplicate).toBe(true);
    const invoice = await api("GET", `/api/jobs/${job.json.id}/invoice.pdf`, owner);
    expect(invoice.raw.subarray(0, 4).toString()).toBe("%PDF");
    const handed = await api("POST", `/api/jobs/${job.json.id}/handover`, owner, { collectorName: "Casey Customer", accessories: "Case", discrepancies: "", balanceAcknowledged: true });
    expect(handed.json.status).toBe("collected");
    const closed = await api("GET", `/api/jobs/${job.json.id}`, owner);
    expect(closed.json.job.tray).toBeNull();
    expect(closed.json.reservations.every((row: { status: string }) => row.status !== "reserved")).toBe(true);
    const openJobs = await api("GET", "/api/jobs", owner);
    expect(openJobs.json.jobs.some((row: { number: string }) => row.number === job.json.number)).toBe(false);
    const searched = await api("GET", `/api/jobs?q=${job.json.number}`, owner);
    expect(searched.json.jobs.some((row: { number: string }) => row.number === job.json.number)).toBe(true);
    expect(closed.json.payments.some((row: { kind: string; sandbox: number }) => row.kind === "repair" && row.sandbox === 1)).toBe(true);
    const secondView = await api("GET", `/api/jobs/${job.json.number}`, tech);
    expect(secondView.json.job.number).toBe(job.json.number);
    await api("PUT", "/api/settings/pricing", owner, { shopMarkupBps: 5000, gstRegistered: true, gstRateBps: 1000, defaultLabourCents: 8000 });
    const frozen = await api("GET", `/api/jobs/${job.json.id}`, owner);
    expect(frozen.json.invoice.total_cents).toBe(13800);
    const refund = await api("POST", `/api/payments/${diag.json.paymentId}/refund`, owner, { amountCents: 3000 }, { "idempotency-key": "refund-diag" });
    expect(refund.status).toBe(200);
    const afterRefund = await api("GET", `/api/jobs/${job.json.id}`, owner);
    expect(afterRefund.json.money.creditCents).toBe(0);
    expect(afterRefund.json.money.squareRepairCents).toBe(3000);
    expect((await api("POST", `/api/payments/${diag.json.paymentId}/refund`, tech, { amountCents: 100 }, { "idempotency-key": "refund-tech" })).status).toBe(403);

    expect(other.json.id).toBeTruthy();
  });

  it("keeps standalone POS free of labour and handles stock, receipts, reviews, and backup", async () => {
    const sale = await api("POST", "/api/pos/scan", owner, { barcode: "9310000000013" });
    expect(sale.json.lines.some((line: { kind: string }) => line.kind === "labour")).toBe(false);
    expect(sale.json.totalCents).toBeGreaterThan(0);

    await api("POST", "/api/parts/part-ip13-oled/stock", owner, { kind: "count", qty: 1, note: "Count" });
    const a = await api("POST", "/api/jobs", owner, {
      customer: { name: "A", phone: "0412000001" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen",
      intakeMode: "repair",
    });
    const b = await api("POST", "/api/jobs", owner, {
      customer: { name: "B", phone: "0412000002" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen",
      intakeMode: "repair",
    });
    for (const id of [a.json.id, b.json.id]) {
      await api("POST", `/api/jobs/${id}/terms`, owner, { method: "in_person" });
      await api("POST", `/api/jobs/${id}/quote/scan`, owner, { barcode: "9310000000013" });
      await api("POST", `/api/jobs/${id}/quote/issue`, owner);
    }
    const first = await api("POST", `/api/jobs/${a.json.id}/quote/approve`, owner, {}, { "idempotency-key": "stock-a" });
    const second = await api("POST", `/api/jobs/${b.json.id}/quote/approve`, owner, {}, { "idempotency-key": "stock-b" });
    const short = [first.json.shortfalls?.length ?? 0, second.json.shortfalls?.length ?? 0];
    expect(short.reduce((sum: number, value: number) => sum + value, 0)).toBe(1);

    const ordered = await api("POST", "/api/supplier-orders", owner, { jobId: b.json.id, partId: "part-ip13-oled", supplier: "Screens", qty: 2, eta: "2026-12-01" });
    await api("POST", `/api/jobs/${b.json.id}/status`, owner, { status: "cancelled", note: "Customer cancelled" });
    const received = await api("POST", `/api/supplier-orders/${ordered.json.id}/receive`, owner, { qty: 1 }, { "idempotency-key": "recv-1" });
    expect(received.json.allocatedToJob).toBe(0);
    expect(received.json.availableAdded).toBe(1);
    const again = await api("POST", `/api/supplier-orders/${ordered.json.id}/receive`, owner, { qty: 1 }, { "idempotency-key": "recv-1" });
    expect(again.json.qtyReceived).toBe(received.json.qtyReceived);

    const kept = await api("POST", "/api/jobs", owner, {
      customer: { name: "C", phone: "0412000003" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen",
      intakeMode: "repair",
    });
    const emptyPart = await api("POST", "/api/parts", owner, {
      sku: "EMPTY-1",
      barcode: "9310000000099",
      name: "Empty stock screen",
      models: "iPhone 13",
      grade: "Soft OLED",
      costCents: 8000,
      reorderPoint: 1,
    });
    expect(emptyPart.status).toBe(200);
    await api("POST", `/api/jobs/${kept.json.id}/terms`, owner, { method: "email" });
    await api("POST", `/api/jobs/${kept.json.id}/quote/scan`, owner, { barcode: "9310000000099" });
    await api("POST", `/api/jobs/${kept.json.id}/quote/issue`, owner);
    const waiting = await api("POST", `/api/jobs/${kept.json.id}/quote/approve`, owner, {}, { "idempotency-key": "stock-c" });
    expect(waiting.status, JSON.stringify(waiting.json)).toBe(200);
    expect(waiting.json.shortfalls[0].shortfall).toBe(1);
    const inbound = await api("POST", "/api/supplier-orders", owner, { jobId: kept.json.id, partId: emptyPart.json.id, supplier: "Screens", qty: 2, eta: "2026-12-02" });
    const partial = await api("POST", `/api/supplier-orders/${inbound.json.id}/receive`, owner, { qty: 1 }, { "idempotency-key": "recv-c" });
    expect(partial.json.allocatedToJob).toBe(1);

    expect((await api("POST", `/api/jobs/${kept.json.id}/uncollected`, owner, { kind: "surrender" })).status).toBe(409);
    expect((await api("POST", `/api/jobs/${kept.json.id}/uncollected`, owner, { kind: "formal_notice", onDate: "2020-01-15", note: "Posted" })).status).toBe(200);
    expect((await api("POST", `/api/jobs/${kept.json.id}/uncollected`, owner, { kind: "dispose" })).status).toBe(409);
    const reviews = await api("GET", "/api/uncollected/reviews", owner);
    expect(reviews.json.tasks.some((task: { job_id: string }) => task.job_id === kept.json.id)).toBe(true);
    expect((await api("GET", "/api/uncollected/reviews", tech)).status).toBe(403);

    const backup = await api("POST", "/api/admin/backup", owner);
    expect(backup.status).toBe(200);
    const restored = await api("POST", "/api/admin/restore-test", owner, { backupId: backup.json.id });
    expect(restored.status, JSON.stringify(restored.json)).toBe(200);
    expect(restored.json.ok).toBe(true);
    expect(restored.json.jobs).toBeGreaterThan(0);
  });
});

function pdfText(buf: Buffer) {
  return buf.toString("latin1").replace(/<([0-9A-Fa-f]+)>/g, (_match, hex: string) => Buffer.from(hex, "hex").toString("latin1"));
}
