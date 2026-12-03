/**
 * Ops Complete 2.0.16 — SMS polish, auto ladder, supplier POs, commission,
 * customer portal (quote + deposit), scheduled backup, multi-shop depth,
 * part RMA, weekly revenue report, demo/tour mode.
 */
import { can, formatAud, JOB_STATUS_LABEL, type JobStatus } from "@workshop/domain";
import { copyFile, mkdir, writeFile, readFile } from "node:fs/promises";
import path from "node:path";
import type { Db } from "./db.js";
import { createBackup, approveQuote, declineQuote } from "./commands.js";
import { documentPdf } from "./pdf.js";
import { getSmsIntegration } from "./integrations.js";
import { runUncollectedStep, uncollectedLadder } from "./bench-pack.js";
import {
  HttpError,
  audit,
  brisbaneToday,
  id,
  many,
  nowIso,
  num,
  one,
  putSetting,
  randomToken,
  setting,
  sha256,
  str,
  DEFAULT_SHOP,
  type Actor,
} from "./util.js";

function addDays(isoDate: string, days: number) {
  const d = new Date(`${isoDate}T12:00:00+10:00`);
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
}

export async function ensureOpsCompleteDefaults(db: Db) {
  if ((await setting(db, "ladder_auto", null as unknown as { enabled: boolean } | null)) == null) {
    await putSetting(db, "ladder_auto", { enabled: true, quietStartHour: 21, quietEndHour: 8 });
  }
  if ((await setting(db, "backup_schedule", null as unknown as object | null)) == null) {
    await putSetting(db, "backup_schedule", {
      enabled: true,
      everyHours: 24,
      copyToPath: "",
      lastRunAt: null as string | null,
    });
  }
  if ((await setting(db, "commission_defaults", null as unknown as object | null)) == null) {
    await putSetting(db, "commission_defaults", { rateBps: 500, labourOnly: false });
  }
  if ((await setting(db, "tour_steps", null as unknown as object | null)) == null) {
    await putSetting(db, "tour_steps", DEFAULT_TOUR);
  }
}

export const DEFAULT_TOUR = [
  { id: "home", title: "Home", body: "Start here each morning — bookings, open jobs, ready pickup, handoffs, and the day sheet." },
  { id: "book", title: "Book in", body: "Use Express lanes for Screen / Battery / Liquid. Photos and function tests are required before check-in." },
  { id: "quotes", title: "Quotes", body: "Soft quotes stay off the floor. Convert when the customer books in." },
  { id: "pickup", title: "Pickup", body: "Nudge ready customers. The uncollected ladder sends day 3 / 7 / 14 reminders." },
  { id: "parts", title: "Parts ETA", body: "Track supplier orders. When the last piece lands, the customer gets an SMS." },
  { id: "inventory", title: "Inventory", body: "Add parts, run stocktake, and convert trade-ins to shelf SKUs from Owner hub." },
  { id: "owner", title: "Owner hub", body: "Till count, referrals, weekly revenue, backups, and commission live here." },
  { id: "shift", title: "Shift", body: "Open/close checklists, leave tech handoffs, and read counter scripts." },
];

/* ─── SMS polish ─────────────────────────────────────────────────────── */

export async function smsHealth(db: Db) {
  const sms = await getSmsIntegration(db);
  const configured = Boolean(sms.apiKey && (sms.provider === "twilio" ? sms.accountSid : sms.apiUrl));
  const recent = await many(
    db,
    `SELECT id, job_id, template, to_phone, status, provider_id, created_at, body
     FROM sms_messages ORDER BY created_at DESC LIMIT 30`,
  );
  const failed = recent.filter((r) => str(r.status) === "failed").length;
  const simulated = recent.filter((r) => str(r.status) === "simulated").length;
  return {
    configured,
    provider: sms.provider,
    from: sms.from || null,
    mode: configured ? "live" : "simulated",
    hint: configured
      ? "SMS keys are set — messages go to the provider."
      : "No SMS keys yet — messages are saved as simulated. Add Twilio or Generic HTTP in Settings → Integrations.",
    recentFailed: failed,
    recentSimulated: simulated,
    recent: recent.map((r) => ({
      id: str(r.id),
      jobId: r.job_id ? str(r.job_id) : null,
      template: str(r.template),
      to: str(r.to_phone),
      status: str(r.status),
      statusLabel: smsStatusLabel(str(r.status)),
      providerId: r.provider_id ? str(r.provider_id) : null,
      at: str(r.created_at),
      preview: str(r.body).slice(0, 80),
    })),
  };
}

export function smsStatusLabel(status: string) {
  switch (status) {
    case "submitted":
      return "Sent to provider";
    case "failed":
      return "Failed — check SMS keys / provider";
    case "simulated":
      return "Simulated (no SMS keys configured)";
    case "queued":
      return "Queued";
    default:
      return status;
  }
}

export async function recentJobSms(db: Db, jobId: string) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const rows = await many(
    db,
    `SELECT id, template, status, to_phone, created_at, provider_id, body FROM sms_messages
     WHERE job_id = $1 ORDER BY created_at DESC LIMIT 20`,
    [str(job.id)],
  );
  return {
    messages: rows.map((r) => ({
      id: str(r.id),
      template: str(r.template),
      status: str(r.status),
      statusLabel: smsStatusLabel(str(r.status)),
      to: str(r.to_phone),
      at: str(r.created_at),
      providerId: r.provider_id ? str(r.provider_id) : null,
      preview: str(r.body).slice(0, 100),
    })),
  };
}

/* ─── Auto ladder ────────────────────────────────────────────────────── */

export async function getLadderAuto(db: Db) {
  return (await setting(db, "ladder_auto", { enabled: true, quietStartHour: 21, quietEndHour: 8 })) as {
    enabled: boolean;
    quietStartHour: number;
    quietEndHour: number;
  };
}

export async function setLadderAuto(db: Db, actor: Actor, enabled: boolean) {
  if (!can(actor.role, "users.manage") && !can(actor.role, "reports.view")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const cur = await getLadderAuto(db);
  const next = { ...cur, enabled };
  await putSetting(db, "ladder_auto", next);
  await audit(db, actor.id, "ladder_auto.save", "settings", "ladder_auto", { enabled });
  return next;
}

export async function setJobLadderOptOut(db: Db, actor: Actor, jobId: string, optOut: boolean) {
  const job = await one(db, `SELECT id FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  await db.query(`UPDATE jobs SET ladder_opt_out = $2, updated_at = $3 WHERE id = $1`, [
    str(job.id),
    optOut ? 1 : 0,
    nowIso(),
  ]);
  await audit(db, actor.id, "job.ladder_opt_out", "job", str(job.id), { optOut });
  return { ok: true, ladderOptOut: optOut };
}

export async function runDueLadderAutos(db: Db, actor: Actor) {
  const cfg = await getLadderAuto(db);
  if (!cfg.enabled) return { ran: 0, skipped: "disabled" as const };
  const hour = new Date(
    new Date().toLocaleString("en-US", { timeZone: "Australia/Brisbane" }),
  ).getHours();
  const quiet =
    cfg.quietStartHour > cfg.quietEndHour
      ? hour >= cfg.quietStartHour || hour < cfg.quietEndHour
      : hour >= cfg.quietStartHour && hour < cfg.quietEndHour;
  if (quiet) return { ran: 0, skipped: "quiet_hours" as const };

  const ladder = await uncollectedLadder(db);
  let ran = 0;
  const results: { stepId: string; number: string; ok: boolean; error?: string }[] = [];
  for (const step of ladder.steps.filter((s) => s.due && !s.sentAt)) {
    const job = await one(db, `SELECT ladder_opt_out, number FROM jobs WHERE id = $1`, [step.jobId]);
    if (job && num(job.ladder_opt_out) === 1) {
      results.push({ stepId: step.id, number: str(job.number), ok: false, error: "opted out" });
      continue;
    }
    try {
      await runUncollectedStep(db, actor, step.id);
      ran += 1;
      results.push({ stepId: step.id, number: step.number, ok: true });
    } catch (err) {
      results.push({
        stepId: step.id,
        number: step.number,
        ok: false,
        error: err instanceof HttpError ? err.message : "send failed",
      });
    }
  }
  return { ran, results };
}

/* ─── Supplier PO + digest ───────────────────────────────────────────── */

export async function supplierPoPdf(db: Db, orderId: string) {
  const order = await one(
    db,
    `SELECT o.*, p.name AS part_name, p.sku, p.cost_cents, j.number AS job_number
     FROM supplier_orders o
     JOIN parts p ON p.id = o.part_id
     LEFT JOIN jobs j ON j.id = o.job_id
     WHERE o.id = $1`,
    [orderId],
  );
  if (!order) throw new HttpError(404, "Supplier order not found.");
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const qty = num(order.qty);
  const unit = num(order.cost_cents);
  const total = qty * unit;
  const bytes = await documentPdf({
    shopName: shop.name || "Workshop",
    title: `Purchase order · ${str(order.id).slice(0, 8).toUpperCase()}`,
    subtitle: `Supplier: ${str(order.supplier)}`,
    meta: [
      `Created ${str(order.created_at).slice(0, 10)}`,
      order.eta ? `ETA ${str(order.eta)}` : "ETA not set",
      order.job_number ? `For job ${str(order.job_number)}` : "Stock order",
      `Status: ${str(order.status)}`,
    ],
    lines: [
      {
        description: `${str(order.part_name)} (${str(order.sku)})`,
        qty,
        amountCents: total,
      },
    ],
    totals: [
      { label: "Unit cost", cents: unit },
      { label: "Order total", cents: total },
    ],
    notice: "Please confirm availability and ship to the workshop address on file.",
  });
  return { bytes, filename: `po-${str(order.id).slice(0, 8)}.pdf` };
}

export async function partsExpectedDigest(db: Db) {
  const today = brisbaneToday();
  const board = await many(
    db,
    `SELECT o.id, o.eta, o.qty, o.qty_received, o.supplier, o.status,
            p.name AS part_name, p.sku, j.number AS job_number, c.name AS customer_name
     FROM supplier_orders o
     JOIN parts p ON p.id = o.part_id
     LEFT JOIN jobs j ON j.id = o.job_id
     LEFT JOIN customers c ON c.id = j.customer_id
     WHERE o.status IN ('ordered','partial')
       AND o.eta IS NOT NULL AND o.eta <> '' AND o.eta <= $1
     ORDER BY o.eta, o.supplier`,
    [today],
  );
  return {
    day: today,
    count: board.length,
    orders: board.map((row) => ({
      id: str(row.id),
      eta: str(row.eta),
      overdue: str(row.eta) < today,
      supplier: str(row.supplier),
      partName: str(row.part_name),
      sku: str(row.sku),
      qty: num(row.qty),
      qtyReceived: num(row.qty_received),
      jobNumber: row.job_number ? str(row.job_number) : null,
      customerName: row.customer_name ? str(row.customer_name) : null,
      displayLine: `${str(row.supplier)} · ${str(row.part_name)} · ETA ${str(row.eta)}${
        row.job_number ? ` · ${str(row.job_number)}` : ""
      }${str(row.eta) < today ? " · OVERDUE" : " · DUE TODAY"}`,
    })),
  };
}

/* ─── Commission ─────────────────────────────────────────────────────── */

export async function commissionReport(db: Db, actor: Actor, from: string, to: string) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const defaults = (await setting(db, "commission_defaults", { rateBps: 500, labourOnly: false })) as {
    rateBps: number;
    labourOnly: boolean;
  };
  const techs = await many(db, `SELECT id, name, role, commission_bps FROM users WHERE active = 1`);
  const rows = [];
  for (const tech of techs) {
    if (!["technician", "owner", "admin", "counter"].includes(str(tech.role))) continue;
    const completed = await many(
      db,
      `SELECT j.id, j.number, j.brand, j.model, j.fault, h.at AS handed_at
       FROM handovers h
       JOIN jobs j ON j.id = h.job_id
       WHERE h.at >= $1 AND h.at < $2
         AND (j.assignee_id = $3 OR h.staff_user_id = $3)
       ORDER BY h.at`,
      [`${from}T00:00:00`, `${addDays(to, 1)}T00:00:00`, str(tech.id)],
    );
    let revenueCents = 0;
    let labourCents = 0;
    for (const job of completed) {
      const inv = await one(
        db,
        `SELECT COALESCE(SUM(amount_cents),0)::int AS paid FROM payments
         WHERE job_id = $1 AND status IN ('captured','succeeded','paid','completed')`,
        [str(job.id)],
      );
      revenueCents += num(inv?.paid);
      const labour = await one(
        db,
        `SELECT COALESCE(SUM(ql.unit_cents * ql.qty),0)::int AS labour
         FROM quote_lines ql JOIN quotes q ON q.id = ql.quote_id
         WHERE q.job_id = $1 AND q.status = 'approved' AND ql.kind = 'labour'`,
        [str(job.id)],
      );
      labourCents += num(labour?.labour);
    }
    const rateBps = num(tech.commission_bps) > 0 ? num(tech.commission_bps) : defaults.rateBps;
    const base = defaults.labourOnly ? labourCents : revenueCents;
    const commissionCents = Math.round((base * rateBps) / 10000);
    rows.push({
      userId: str(tech.id),
      name: str(tech.name),
      role: str(tech.role),
      jobs: completed.length,
      revenueCents,
      labourCents,
      rateBps,
      commissionCents,
      jobsDetail: completed.slice(0, 40).map((j) => ({
        id: str(j.id),
        number: str(j.number),
        device: `${str(j.brand)} ${str(j.model)}`.trim(),
        at: str(j.handed_at),
      })),
      displayLine: `${str(tech.name)} · ${completed.length} jobs · ${formatAud(commissionCents)} (${(rateBps / 100).toFixed(1)}%)`,
    });
  }
  rows.sort((a, b) => b.commissionCents - a.commissionCents);
  return { from, to, rateDefaultBps: defaults.rateBps, labourOnly: defaults.labourOnly, staff: rows };
}

export async function setUserCommission(db: Db, actor: Actor, userId: string, commissionBps: number) {
  if (!can(actor.role, "users.manage")) throw new HttpError(403, "You do not have permission to do that.");
  const user = await one(db, `SELECT id FROM users WHERE id = $1`, [userId]);
  if (!user) throw new HttpError(404, "User not found.");
  await db.query(`UPDATE users SET commission_bps = $2 WHERE id = $1`, [userId, Math.max(0, Math.min(5000, commissionBps))]);
  return { ok: true, commissionBps };
}

/* ─── Customer portal (quote + deposit) ──────────────────────────────── */

export async function createCustomerPortal(db: Db, actor: Actor, jobId: string, baseUrl: string) {
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1 OR number = $1`, [jobId]);
  if (!job) throw new HttpError(404, "Job not found.");
  const token = randomToken();
  const expires = new Date(Date.now() + 14 * 86400000).toISOString();
  const portalId = id();
  await db.query(
    `INSERT INTO customer_portals(id, job_id, token, created_at, expires_at, created_by)
     VALUES ($1,$2,$3,$4,$5,$6)`,
    [portalId, str(job.id), token, nowIso(), expires, actor.id],
  );
  const url = `${baseUrl.replace(/\/$/, "")}/p/${token}`;
  await audit(db, actor.id, "portal.create", "job", str(job.id), {});
  return { id: portalId, url, token, expiresAt: expires };
}

export async function portalSnapshot(db: Db, token: string) {
  const portal = await one(db, `SELECT * FROM customer_portals WHERE token = $1`, [token]);
  if (!portal) return { state: "missing" as const };
  if (str(portal.expires_at) < nowIso()) return { state: "expired" as const };
  const job = await one(db, `SELECT * FROM jobs WHERE id = $1`, [str(portal.job_id)]);
  if (!job) return { state: "missing" as const };
  const customer = await one(db, `SELECT * FROM customers WHERE id = $1`, [str(job.customer_id)]);
  const shop = await setting(db, "shop", DEFAULT_SHOP);
  const quote = await one(
    db,
    `SELECT * FROM quotes WHERE job_id = $1 AND status IN ('issued','approved','draft') ORDER BY
       CASE status WHEN 'issued' THEN 0 WHEN 'approved' THEN 1 ELSE 2 END, version DESC LIMIT 1`,
    [str(job.id)],
  );
  const lines = quote
    ? await many(db, `SELECT * FROM quote_lines WHERE quote_id = $1 ORDER BY position`, [str(quote.id)])
    : [];
  const paid = await one(
    db,
    `SELECT COALESCE(SUM(amount_cents),0)::int AS paid FROM payments
     WHERE job_id = $1 AND status IN ('captured','succeeded','paid','completed')`,
    [str(job.id)],
  );
  const status = str(job.status) as JobStatus;
  const suggestedDeposit = quote
    ? Math.min(Math.round(num(quote.total_cents) * 0.3), Math.max(0, num(quote.total_cents) - num(paid?.paid)))
    : 0;
  return {
    state: "open" as const,
    token,
    shopName: shop.name || "Workshop",
    shopPhone: shop.phone || "",
    jobId: str(job.id),
    jobNumber: str(job.number),
    device: `${str(job.brand)} ${str(job.model)}`.trim(),
    status,
    statusLabel: JOB_STATUS_LABEL[status] ?? status,
    customerName: customer ? str(customer.name) : "",
    quoteStatus: quote ? str(quote.status) : null,
    quoteId: quote ? str(quote.id) : null,
    lines: lines.map((l) => ({
      description: str(l.description),
      qty: num(l.qty),
      amountCents: num(l.unit_cents) * num(l.qty),
      kind: str(l.kind),
    })),
    totalCents: quote ? num(quote.total_cents) : 0,
    totalLabel: quote ? formatAud(num(quote.total_cents)) : "",
    paidCents: num(paid?.paid),
    suggestedDepositCents: suggestedDeposit,
    suggestedDepositLabel: formatAud(suggestedDeposit),
    canApprove: quote ? str(quote.status) === "issued" : false,
    canDeposit: Boolean(quote) && suggestedDeposit > 0,
  };
}

export function portalPageHtml(snap: Awaited<ReturnType<typeof portalSnapshot>>): string {
  if (snap.state !== "open") {
    const msg =
      snap.state === "expired"
        ? "This customer link has expired. Ask the shop for a new one."
        : "This link is not valid.";
    return `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Workshop</title>
<style>body{font-family:Segoe UI,sans-serif;background:#f4f6f8;padding:32px;color:#1c2430}</style></head><body><h1>${msg}</h1></body></html>`;
  }
  const lines = snap.lines
    .map((l) => `<tr><td>${esc(l.description)}</td><td>${l.qty}</td><td>${esc(formatAud(l.amountCents))}</td></tr>`)
    .join("");
  const approve =
    snap.canApprove
      ? `<form method="post" action="/p/${esc(snap.token)}/approve"><button type="submit">Approve quote</button></form>
         <form method="post" action="/p/${esc(snap.token)}/decline"><button type="submit" class="secondary">Decline</button></form>`
      : snap.quoteStatus === "approved"
        ? `<p class="ok">Quote approved. Thanks.</p>`
        : snap.quoteStatus
          ? `<p>Quote status: ${esc(snap.quoteStatus)}</p>`
          : `<p>No quote issued yet — check back soon.</p>`;
  const deposit =
    snap.canDeposit
      ? `<form method="post" action="/p/${esc(snap.token)}/deposit" class="card">
           <h2>Pay a deposit</h2>
           <p>Suggested deposit ${esc(snap.suggestedDepositLabel)}. Pay in store or transfer, then confirm here.</p>
           <label>Amount (AUD dollars)<input name="amountDollars" type="number" step="0.01" min="1" value="${(snap.suggestedDepositCents / 100).toFixed(2)}" required/></label>
           <label>How you paid
             <select name="method"><option value="transfer">Bank transfer</option><option value="card">Card</option><option value="cash">Cash in store</option></select>
           </label>
           <label>Your name<input name="payerName" required placeholder="Name on the payment"/></label>
           <button type="submit">Confirm deposit</button>
         </form>`
      : "";
  return `<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>${esc(snap.shopName)} · ${esc(snap.jobNumber)}</title>
<style>
body{margin:0;font-family:Segoe UI,system-ui,sans-serif;background:#f4f6f8;color:#1c2430}
main{max-width:40rem;margin:auto;padding:24px 16px 48px}
.badge{display:inline-block;background:#1f6feb;color:#fff;padding:6px 12px;border-radius:999px;font-size:.85rem}
.card{background:#fff;border-radius:12px;padding:16px;margin:14px 0;box-shadow:0 1px 3px rgba(0,0,0,.06)}
table{width:100%;border-collapse:collapse}td{padding:8px;border-bottom:1px solid #e4e8ee}
button{background:#1f6feb;color:#fff;border:0;border-radius:8px;padding:12px 16px;font-size:1rem;margin:8px 8px 0 0}
button.secondary{background:#fff;color:#1c2430;border:1px solid #c5ceda}
input,select{font:inherit;padding:10px;width:100%;box-sizing:border-box;margin-top:4px}
label{display:block;margin-top:12px}.ok{color:#0a7a3e;font-weight:600}
</style></head><body><main>
<p>${esc(snap.shopName)}${snap.shopPhone ? ` · ${esc(snap.shopPhone)}` : ""}</p>
<span class="badge">${esc(snap.statusLabel)}</span>
<h1>${esc(snap.jobNumber)}</h1>
<p>${esc(snap.device)} · ${esc(snap.customerName)}</p>
<div class="card">
<h2>Quote</h2>
<table><tbody>${lines || "<tr><td colspan=3>No lines yet</td></tr>"}</tbody></table>
<p><strong>Total ${esc(snap.totalLabel || "—")}</strong> · Paid ${esc(formatAud(snap.paidCents))}</p>
${approve}
</div>
${deposit}
<p style="opacity:.65;font-size:.85rem">This secure link is for you only. It expires in 14 days.</p>
</main></body></html>`;
}

function esc(value: unknown): string {
  return String(value ?? "").replace(/[&<>"']/g, (char) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[char] ?? char);
}

async function portalStaffActor(db: Db): Promise<Actor> {
  const owner = await one(db, `SELECT id, name, email, role FROM users WHERE role = 'owner' AND active = 1 LIMIT 1`);
  if (!owner) throw new HttpError(409, "Shop is not set up.");
  return { id: str(owner.id), name: str(owner.name), email: str(owner.email), role: str(owner.role) as Actor["role"] };
}

export async function portalApprove(db: Db, token: string) {
  const snap = await portalSnapshot(db, token);
  if (snap.state !== "open" || !snap.canApprove || !snap.quoteId) throw new HttpError(409, "Quote cannot be approved on this link.");
  const actor = await portalStaffActor(db);
  // Ensure terms are recorded so approveQuote can reserve stock (customer portal acceptance).
  const job = await one(db, `SELECT terms_delivered_at FROM jobs WHERE id = $1`, [snap.jobId]);
  if (job && !job.terms_delivered_at) {
    await db.query(`UPDATE jobs SET terms_delivered_at = $2, terms_method = COALESCE(NULLIF(terms_method,''), 'portal') WHERE id = $1`, [
      snap.jobId,
      nowIso(),
    ]);
  }
  const { recordQuoteAcceptance } = await import("./quote-complete.js");
  await recordQuoteAcceptance(db, actor, snap.jobId, {
    method: "portal",
    customerName: snap.customerName || "",
  });
  await approveQuote(db, actor, snap.jobId, `portal-approve:${snap.quoteId}`);
  await audit(db, actor.id, "portal.approve", "job", snap.jobId, { token });
  return { ok: true };
}

export async function portalDecline(db: Db, token: string) {
  const snap = await portalSnapshot(db, token);
  if (snap.state !== "open" || !snap.canApprove) throw new HttpError(409, "Quote cannot be declined on this link.");
  const actor = await portalStaffActor(db);
  try {
    await declineQuote(db, actor, snap.jobId);
  } catch {
    if (snap.quoteId) await db.query(`UPDATE quotes SET status = 'declined', decided_at = $2 WHERE id = $1`, [snap.quoteId, nowIso()]);
  }
  await audit(db, actor.id, "portal.decline", "job", snap.jobId, { token });
  return { ok: true };
}

/** Staff confirms a pending portal deposit after verifying funds (cash/transfer). */
export async function confirmPendingDeposit(db: Db, actor: Actor, paymentId: string) {
  if (!can(actor.role, "payments.take")) throw new HttpError(403, "You do not have permission to confirm payments.");
  const row = await one(db, `SELECT * FROM payments WHERE id = $1`, [paymentId]);
  if (!row) throw new HttpError(404, "Payment not found.");
  if (str(row.status) === "confirmed") return { ok: true, paymentId, status: "confirmed", already: true };
  if (str(row.status) !== "pending") throw new HttpError(409, `Cannot confirm a payment in status ${str(row.status)}.`);
  if (str(row.method) === "card") {
    throw new HttpError(409, "Card payments must be confirmed by the payment provider, not manually.");
  }
  const at = nowIso();
  await db.query(`UPDATE payments SET status = 'confirmed', confirmed_at = $2 WHERE id = $1 AND status = 'pending'`, [
    paymentId,
    at,
  ]);
  await audit(db, actor.id, "payment.deposit_confirm", "payment", paymentId, {
    jobId: str(row.job_id),
    amountCents: num(row.amount_cents),
    method: str(row.method),
  });
  return { ok: true, paymentId, status: "confirmed", already: false };
}

/**
 * Customer portal deposit request.
 * Never inserts a confirmed payment from an unverified customer POST.
 * Cash / transfer: create a pending request for staff confirmation.
 * Card: must go through Square (or other verified provider) — not this form.
 */
export async function portalDeposit(
  db: Db,
  token: string,
  input: { amountDollars: number; method: string; payerName: string },
) {
  const { assertNotTrainingBlocked } = await import("./training-mode.js");
  await assertNotTrainingBlocked(db, "payment");
  const snap = await portalSnapshot(db, token);
  if (snap.state !== "open") throw new HttpError(409, "Link is not valid.");
  const cents = Math.round(Number(input.amountDollars) * 100);
  if (!Number.isFinite(cents) || cents < 100) throw new HttpError(400, "Enter a deposit of at least $1.");
  if (!input.payerName?.trim()) throw new HttpError(400, "Enter the payer name.");
  const actor = await portalStaffActor(db);
  const method = ["cash", "card", "transfer"].includes(input.method) ? input.method : "transfer";
  if (method === "card") {
    throw new HttpError(
      400,
      "Card deposits must be taken on the Square Terminal or a verified online payment link — not confirmed from this form.",
    );
  }
  const idem = `portal-dep-req:${token}:${cents}:${method}:${input.payerName.trim().toLowerCase()}`;
  const existing = await one(db, `SELECT id, status FROM payments WHERE idempotency_key = $1`, [idem]);
  if (existing) {
    return {
      ok: true,
      amountCents: cents,
      status: str(existing.status),
      paymentId: str(existing.id),
      message: "Deposit request already recorded — waiting for staff confirmation.",
    };
  }
  const payId = id();
  const at = nowIso();
  await db.query(
    `INSERT INTO payments(id, job_id, kind, amount_cents, method, status, idempotency_key, created_at)
     VALUES ($1,$2,'deposit',$3,$4,'pending',$5,$6)`,
    [payId, snap.jobId, cents, method, idem, at],
  );
  await db.query(`INSERT INTO job_notes(id, job_id, at, actor_id, body) VALUES ($1,$2,$3,$4,$5)`, [
    id(),
    snap.jobId,
    at,
    actor.id,
    `Portal deposit REQUEST ${formatAud(cents)} via ${method} · ${input.payerName.trim()} — awaiting staff confirmation (not paid yet).`,
  ]);
  await audit(db, actor.id, "portal.deposit_request", "job", snap.jobId, { cents, method, paymentId: payId });
  return {
    ok: true,
    amountCents: cents,
    status: "pending",
    paymentId: payId,
    message: "Deposit request submitted. Staff must confirm payment in Workshop OS before the balance updates.",
  };
}

/* ─── Scheduled backup ───────────────────────────────────────────────── */

export async function getBackupSchedule(db: Db) {
  return (await setting(db, "backup_schedule", {
    enabled: true,
    everyHours: 24,
    copyToPath: "",
    lastRunAt: null as string | null,
  })) as { enabled: boolean; everyHours: number; copyToPath: string; lastRunAt: string | null };
}

export async function setBackupSchedule(
  db: Db,
  actor: Actor,
  input: { enabled?: boolean; everyHours?: number; copyToPath?: string },
) {
  if (!can(actor.role, "backup.manage")) throw new HttpError(403, "You do not have permission to do that.");
  const cur = await getBackupSchedule(db);
  const next = {
    enabled: input.enabled ?? cur.enabled,
    everyHours: Math.max(1, Math.min(168, input.everyHours ?? cur.everyHours)),
    copyToPath: input.copyToPath != null ? input.copyToPath.trim() : cur.copyToPath,
    lastRunAt: cur.lastRunAt,
  };
  await putSetting(db, "backup_schedule", next);
  return next;
}

export async function listBackups(db: Db) {
  const rows = await many(db, `SELECT id, created_at, bytes, sha256, path FROM backups ORDER BY created_at DESC LIMIT 40`);
  return {
    backups: rows.map((r) => ({
      id: str(r.id),
      createdAt: str(r.created_at),
      bytes: num(r.bytes),
      sha256: str(r.sha256),
      path: str(r.path),
      displayLine: `${str(r.created_at).slice(0, 19).replace("T", " ")} · ${(num(r.bytes) / 1024).toFixed(1)} KB`,
    })),
  };
}

export async function runScheduledBackup(db: Db, actor: Actor, dataDir: string) {
  const schedule = await getBackupSchedule(db);
  if (!schedule.enabled) return { ran: false, reason: "disabled" as const };
  if (schedule.lastRunAt) {
    const ageH = (Date.now() - Date.parse(schedule.lastRunAt)) / 3600000;
    if (ageH < schedule.everyHours - 0.05) return { ran: false, reason: "not_due" as const, ageH };
  }
  const result = await createBackup(db, actor, path.join(dataDir, "backups"));
  let copiedTo: string | null = null;
  if (schedule.copyToPath) {
    try {
      await mkdir(schedule.copyToPath, { recursive: true });
      const dest = path.join(schedule.copyToPath, `workshop-backup-${result.id}.json`);
      const src = path.join(dataDir, "backups", `${result.id}.json`);
      await copyFile(src, dest);
      copiedTo = dest;
    } catch {
      copiedTo = null;
    }
  }
  await putSetting(db, "backup_schedule", { ...schedule, lastRunAt: nowIso() });
  return { ran: true, backup: result, copiedTo };
}

export async function downloadBackup(db: Db, backupId: string) {
  const backup = await one(db, `SELECT * FROM backups WHERE id = $1`, [backupId]);
  if (!backup) throw new HttpError(404, "Backup not found.");
  const body = await readFile(str(backup.path), "utf8");
  if (sha256(body) !== str(backup.sha256)) throw new HttpError(409, "Backup checksum mismatch.");
  return { body, filename: `workshop-backup-${backupId}.json`, sha256: str(backup.sha256) };
}

/* ─── Multi-shop depth ───────────────────────────────────────────────── */

export async function assignUserShop(db: Db, actor: Actor, userId: string, shopId: string | null) {
  if (!can(actor.role, "users.manage")) throw new HttpError(403, "You do not have permission to do that.");
  await db.query(`UPDATE users SET shop_id = $2 WHERE id = $1`, [userId, shopId]);
  return { ok: true, shopId };
}

export async function setPartShop(db: Db, actor: Actor, partId: string, shopId: string | null) {
  if (!can(actor.role, "stock.adjust") && !can(actor.role, "pricing.manage")) {
    throw new HttpError(403, "You do not have permission to do that.");
  }
  const part = await one(db, `SELECT id FROM parts WHERE id = $1`, [partId]);
  if (!part) throw new HttpError(404, "Part not found.");
  await db.query(`UPDATE parts SET shop_id = $2 WHERE id = $1`, [partId, shopId]);
  return { ok: true, shopId };
}

export async function shopStockSummary(db: Db) {
  const shops = ((await setting(db, "shop_sites", [])) as { id: string; name: string; code: string }[]) || [];
  const rows = [];
  for (const shop of shops) {
    const stock = await one<{ n: number; on_hand: number }>(
      db,
      `SELECT COUNT(*)::int AS n, COALESCE(SUM(on_hand),0)::int AS on_hand FROM parts WHERE active = 1 AND (shop_id = $1 OR shop_id IS NULL)`,
      [shop.id],
    );
    const staff = await one<{ n: number }>(db, `SELECT COUNT(*)::int AS n FROM users WHERE active = 1 AND shop_id = $1`, [
      shop.id,
    ]);
    const openJobs = await one<{ n: number }>(
      db,
      `SELECT COUNT(*)::int AS n FROM jobs WHERE COALESCE(quote_only,0)=0 AND status NOT IN ('collected','cancelled') AND (shop_id = $1 OR shop_id IS NULL)`,
      [shop.id],
    );
    rows.push({
      id: shop.id,
      name: shop.name,
      code: shop.code,
      parts: num(stock?.n),
      onHand: num(stock?.on_hand),
      staff: num(staff?.n),
      openJobs: num(openJobs?.n),
      displayLine: `${shop.name}: ${num(openJobs?.n)} open · ${num(stock?.n)} SKUs · ${num(staff?.n)} staff`,
    });
  }
  return { shops: rows };
}

/* ─── Part RMA ───────────────────────────────────────────────────────── */

export async function createPartRma(
  db: Db,
  actor: Actor,
  input: { partId: string; jobId?: string; qty: number; reason: string; supplier?: string },
) {
  const part = await one(db, `SELECT * FROM parts WHERE id = $1 OR sku = $1`, [input.partId]);
  if (!part) throw new HttpError(404, "Part not found.");
  if (!Number.isInteger(input.qty) || input.qty <= 0) throw new HttpError(400, "Enter a positive quantity.");
  const rmaId = id();
  const supplier = (input.supplier ?? str(part.supplier) ?? "").trim() || "Supplier";
  await db.query(
    `INSERT INTO part_rmas(id, part_id, job_id, qty, reason, supplier, status, created_at, actor_id)
     VALUES ($1,$2,$3,$4,$5,$6,'open',$7,$8)`,
    [rmaId, str(part.id), input.jobId ?? null, input.qty, input.reason.trim(), supplier, nowIso(), actor.id],
  );
  // Move stock out as RMA hold
  const onHand = num(part.on_hand);
  if (onHand >= input.qty) {
    await db.query(`UPDATE parts SET on_hand = on_hand - $2 WHERE id = $1`, [str(part.id), input.qty]);
    await db.query(
      `INSERT INTO stock_movements(id, part_id, at, actor_id, kind, qty, on_hand_after, reserved_after, job_id, note)
       VALUES ($1,$2,$3,$4,'adjust',$5,$6,$7,$8,$9)`,
      [
        id(),
        str(part.id),
        nowIso(),
        actor.id,
        -input.qty,
        onHand - input.qty,
        num(part.reserved),
        input.jobId ?? null,
        `RMA ${rmaId.slice(0, 8)}: ${input.reason.trim()}`,
      ],
    );
  }
  await audit(db, actor.id, "rma.create", "part_rma", rmaId, { partId: str(part.id), qty: input.qty });
  return { id: rmaId, supplier, sku: str(part.sku) };
}

export async function listPartRmas(db: Db) {
  const rows = await many(
    db,
    `SELECT r.*, p.sku, p.name AS part_name, j.number AS job_number
     FROM part_rmas r
     JOIN parts p ON p.id = r.part_id
     LEFT JOIN jobs j ON j.id = r.job_id
     ORDER BY r.created_at DESC LIMIT 100`,
  );
  return {
    rmas: rows.map((r) => ({
      id: str(r.id),
      sku: str(r.sku),
      partName: str(r.part_name),
      qty: num(r.qty),
      reason: str(r.reason),
      supplier: str(r.supplier),
      status: str(r.status),
      jobNumber: r.job_number ? str(r.job_number) : null,
      createdAt: str(r.created_at),
      displayLine: `${str(r.status).toUpperCase()} · ${str(r.sku)} ×${num(r.qty)} · ${str(r.supplier)} · ${str(r.reason)}`,
    })),
  };
}

export async function resolvePartRma(
  db: Db,
  actor: Actor,
  rmaId: string,
  resolution: "credited" | "replaced" | "rejected",
) {
  const rma = await one(db, `SELECT * FROM part_rmas WHERE id = $1`, [rmaId]);
  if (!rma) throw new HttpError(404, "RMA not found.");
  if (str(rma.status) !== "open") throw new HttpError(409, "RMA already resolved.");
  await db.query(`UPDATE part_rmas SET status = $2, resolved_at = $3, resolution = $4 WHERE id = $1`, [
    rmaId,
    resolution,
    nowIso(),
    resolution,
  ]);
  if (resolution === "replaced") {
    const part = await one(db, `SELECT * FROM parts WHERE id = $1`, [str(rma.part_id)]);
    if (part) {
      await db.query(`UPDATE parts SET on_hand = on_hand + $2 WHERE id = $1`, [str(part.id), num(rma.qty)]);
      await db.query(
        `INSERT INTO stock_movements(id, part_id, at, actor_id, kind, qty, on_hand_after, reserved_after, job_id, note)
         VALUES ($1,$2,$3,$4,'receive',$5,$6,$7,NULL,$8)`,
        [
          id(),
          str(part.id),
          nowIso(),
          actor.id,
          num(rma.qty),
          num(part.on_hand) + num(rma.qty),
          num(part.reserved),
          `RMA replacement ${rmaId.slice(0, 8)}`,
        ],
      );
    }
  }
  await audit(db, actor.id, "rma.resolve", "part_rma", rmaId, { resolution });
  return { ok: true, status: resolution };
}

/* ─── Weekly revenue report ──────────────────────────────────────────── */

export async function weeklyRevenueReport(db: Db, actor: Actor, days = 7) {
  if (!can(actor.role, "reports.view")) throw new HttpError(403, "You do not have permission to do that.");
  const to = brisbaneToday();
  const from = addDays(to, -Math.max(1, days) + 1);
  const payments = await many(
    db,
    `SELECT p.amount_cents, p.created_at, j.brand, j.fault, j.model, j.id AS job_id
     FROM payments p
     JOIN jobs j ON j.id = p.job_id
     WHERE p.status IN ('captured','succeeded','paid','completed')
       AND p.created_at >= $1 AND p.created_at < $2
       AND COALESCE(j.quote_only,0) = 0`,
    [`${from}T00:00:00`, `${addDays(to, 1)}T00:00:00`],
  );
  const byBrand = new Map<string, number>();
  const byFault = new Map<string, number>();
  let total = 0;
  for (const row of payments) {
    const cents = num(row.amount_cents);
    total += cents;
    const brand = str(row.brand) || "Unknown";
    const fault = (str(row.fault).split(/[\n;]/)[0] || "Other").trim().slice(0, 40) || "Other";
    byBrand.set(brand, (byBrand.get(brand) ?? 0) + cents);
    byFault.set(fault, (byFault.get(fault) ?? 0) + cents);
  }
  const brands = [...byBrand.entries()]
    .map(([brand, cents]) => ({
      brand,
      cents,
      pct: total ? Math.round((cents / total) * 100) : 0,
      displayLine: `${brand}: ${formatAud(cents)} (${total ? Math.round((cents / total) * 100) : 0}%)`,
    }))
    .sort((a, b) => b.cents - a.cents);
  const faults = [...byFault.entries()]
    .map(([fault, cents]) => ({
      fault,
      cents,
      pct: total ? Math.round((cents / total) * 100) : 0,
      displayLine: `${fault}: ${formatAud(cents)} (${total ? Math.round((cents / total) * 100) : 0}%)`,
    }))
    .sort((a, b) => b.cents - a.cents);
  return {
    from,
    to,
    days,
    totalCents: total,
    totalLabel: formatAud(total),
    paymentCount: payments.length,
    brands,
    faults,
    summary: `${formatAud(total)} across ${payments.length} payments · ${from} → ${to}`,
  };
}

/* ─── Demo / tour ────────────────────────────────────────────────────── */

export async function getTour(db: Db) {
  const steps = (await setting(db, "tour_steps", DEFAULT_TOUR)) as typeof DEFAULT_TOUR;
  return { steps: Array.isArray(steps) && steps.length ? steps : DEFAULT_TOUR };
}

export async function seedDemoShop(db: Db, actor: Actor) {
  if (!can(actor.role, "users.manage") && actor.role !== "owner") {
    throw new HttpError(403, "Only the owner/admin can seed the demo shop.");
  }
  const stamp = Date.now().toString(36).slice(-4).toUpperCase();
  const customers = [
    { name: "Demo Alex Chen", phone: "0400111001" },
    { name: "Demo Jordan Lee", phone: "0400111002" },
    { name: "Demo Sam Rivera", phone: "0400111003" },
  ];
  const created: { customerId: string; jobId: string; number: string }[] = [];
  for (const [i, c] of customers.entries()) {
    const customerId = id();
    await db.query(`INSERT INTO customers(id, name, phone, email, notes, created_at) VALUES ($1,$2,$3,'','Demo seed',$4)`, [
      customerId,
      c.name,
      c.phone,
      nowIso(),
    ]);
    const job = await (
      await import("./commands.js")
    ).createJob(db, actor, {
      customerId,
      deviceType: "phone",
      brand: i === 1 ? "Samsung" : "Apple",
      model: i === 1 ? "Galaxy S24" : i === 2 ? "iPhone 13" : "iPhone 15",
      fault: i === 0 ? "Cracked screen" : i === 1 ? "Battery health" : "Liquid damage — assess",
      intakeMode: "assessment",
      leadSource: i === 0 ? "Google" : i === 1 ? "Walk-by" : "Friend / family",
      expressLane: i === 0 ? "screen" : i === 1 ? "battery" : "liquid",
      intakeChecks: [
        { label: "Powers on", result: "pass" },
        { label: "Display", result: i === 0 ? "fail" : "pass", reason: i === 0 ? "Cracked glass at intake" : undefined },
      ],
      promisedOn: addDays(brisbaneToday(), i + 1),
    });
    created.push({ customerId, jobId: job.id, number: job.number });
  }

  const sku = `DEMO-OLED-${stamp}`;
  const partId = id();
  await db.query(
    `INSERT INTO parts(id, sku, barcode, name, models, grade, supplier, cost_cents, bin, reorder_point, on_hand, reserved, gst_treatment, active)
     VALUES ($1,$2,$3,'Demo iPhone Soft OLED','iPhone 15','Soft','Demo Supplier',8900,'DEMO',2,5,0,'inclusive',1)`,
    [partId, sku, sku],
  );

  await putSetting(db, "demo_seeded_at", nowIso());
  await audit(db, actor.id, "demo.seed", "settings", "demo", { jobs: created.length });
  return {
    ok: true,
    message: `Demo shop ready — ${created.length} tickets, 1 part (${sku}). Signage: look for “Demo” customer names.`,
    jobs: created,
    partSku: sku,
  };
}

/* ─── Background ticks ───────────────────────────────────────────────── */

export function startOpsTimers(db: Db, dataDir: string, getSystemActor: () => Promise<Actor | null>) {
  const hourMs = 60 * 60 * 1000;
  const tick = async () => {
    try {
      const actor = await getSystemActor();
      if (!actor) return;
      await runDueLadderAutos(db, actor);
      await runScheduledBackup(db, actor, dataDir);
    } catch {
      /* never crash the API on background work */
    }
  };
  // First run after short delay, then hourly
  setTimeout(tick, 15_000);
  return setInterval(tick, hourMs);
}
